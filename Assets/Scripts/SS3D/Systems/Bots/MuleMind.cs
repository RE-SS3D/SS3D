using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Area;
using SS3D.Systems.Electricity;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// Server: drives a MULEbot where its <see cref="MuleBrain"/> is sent, does its business at the beacons (/tg/
    /// <c>handle_delivery</c>), pays the cell for every tile, and drops its parts when it is destroyed.
    /// </summary>
    [RequireComponent(typeof(NpcActor), typeof(NpcMover), typeof(MuleControls))]
    public sealed class MuleMind : Actor, INpcMind
    {
        /// <summary>This close to a beacon's middle (m) counts as there.</summary>
        private const float ArrivedDistance = 0.1f;

        /// <summary>It has to get this far (m) before a way that was blocked counts as clear.</summary>
        private const float ClearDistance = 0.5f;

        /// <summary>It sighs no more often than this (s) while it is stuck, and at the third time it is annoyed.</summary>
        private const float SighSeconds = 5f;
        private const int SighsUntilAnnoyed = 3;

        private const float SparkHeight = 0.4f;

        [SerializeField]
        private ObjectAssetReference _sensor;

        [SerializeField]
        private ObjectAssetReference _rod;

        [SerializeField]
        private ObjectAssetReference _cable;

        private readonly List<Vector2Int> _path = new();
        private NpcActor _actor;
        private NpcMover _mover;
        private MuleControls _controls;
        private Vector3? _last;
        private Vector3 _stuckAt;
        private float _nextSigh;
        private int _sighs;
        private bool _soughtHome;

        /// <summary>The beacon it is on its way to; heard once, so a beacon wire cut on the way doesn't stop it (/tg/).</summary>
        private DeliveryBeacon? _target;

        public bool StaysAwake => _controls != null && _controls.IsOn;

        public bool CanMove => _controls.IsOn && _controls.ServerPace() > 0f;

        public Func<Vector2Int, bool> OpensDoor => MuleAccess.OpensDoor;

        private MuleBrain Brain => _controls.Brain;

        protected override void OnAwake()
        {
            base.OnAwake();
            _controls = GetComponent<MuleControls>();
            _mover = GetComponent<NpcMover>();
        }

        public void ServerStart(NpcActor actor) => _actor = actor;

        public NpcIntent ServerThink(in NpcSenses senses, NpcNavigator navigator)
        {
            NpcIntent intent = new() { State = NpcBrainState.Idle, TargetId = -1 };
            PayForDriving(senses.Position);
            Vector2Int here = navigator.ToCell(senses.Position);
            if (!_soughtHome)
            {
                _soughtHome = true;
                Brain.Home = DeliveryBeacons.TryFindBeside(here, out DeliveryBeacon home) ? home.Name : string.Empty;
            }

            if (_controls.IsOn && !_controls.WiringPowered)
            {
                _controls.ServerSwitch(false);
            }

            if (!_controls.IsOn || !TryGetTarget(senses.Now, out DeliveryBeacon beacon))
            {
                _target = _controls.IsOn && Brain.Errand != MuleErrand.None ? _target : null;
                return intent;
            }

            if (IsAt(beacon, senses.Position, navigator))
            {
                Arrive(beacon);
                return intent;
            }

            WatchTheWay(senses, here, beacon, navigator);
            if (CanMove)
            {
                intent.State = NpcBrainState.Wander;
                intent.HasGoal = true;
                intent.Goal = navigator.ToWorld(beacon.Cell);
            }

            return intent;
        }

        public void ServerPause()
        {
            _last = null;
            Brain.Stop();
        }

        public void ServerHit(in CreatureHit hit)
        {
            _controls.ServerRefreshDamage();
            if (hit.Brute + hit.Burn > 0f && !_actor.IsDead)
            {
                Spark();
            }
        }

        public void ServerDestroyed()
        {
            Brain.Stop();
            _controls.Load.ServerPutDown();
            _controls.Cell.ServerLetCellFall();
            Spark();
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.MuleBlowsApart, _actor.NetworkObject, null, null, ActionVisibility.Public);
            }

            if (SubSystems.TryGet(out ItemSubSystem items))
            {
                Drop(items, _sensor);
                Drop(items, _rod);
                Drop(items, _rod);
                Drop(items, _cable);
            }
        }

        /// <summary>The beacon it is sent to, looked up when it sets off. None: it doesn't hear them, or the map has it no more.</summary>
        private bool TryGetTarget(float now, out DeliveryBeacon beacon)
        {
            beacon = default;
            if (Brain.Errand == MuleErrand.None)
            {
                return false;
            }

            if (_target is { } known && known.Name == Brain.Target)
            {
                beacon = known;
                return true;
            }

            if (!_controls.ServerHearsBeacons())
            {
                return false;
            }

            if (!DeliveryBeacons.TryFind(Brain.Target, out beacon))
            {
                GetStuck(MuleMode.Unreachable, now);
                return false;
            }

            _target = beacon;
            _sighs = 0;
            return true;
        }

        private static bool IsAt(in DeliveryBeacon beacon, Vector3 position, NpcNavigator navigator)
        {
            Vector3 off = position - navigator.ToWorld(beacon.Cell);
            off.y = 0f;
            return off.sqrMagnitude <= ArrivedDistance * ArrivedDistance;
        }

        /// <summary>What it does at a beacon: unloads, or takes the crate beside it, then goes home or waits.</summary>
        private void Arrive(in DeliveryBeacon beacon)
        {
            MuleLoad load = _controls.Load;
            switch (Brain.Arrive(load.IsLoaded))
            {
                case MuleArrival.Unload:
                    MuleSounds.Play(MuleSounds.Chime, transform.position);
                    _controls.ServerReport($"Destination {beacon.Name} reached. Unloading {load.LoadName}.");
                    load.ServerPutDown(beacon.LoadCell);
                    break;
                case MuleArrival.PickUp when CrateOn(beacon.LoadCell) is { } crate && _controls.ServerLoad(crate):
                    _controls.ServerReport($"Now loading {load.LoadName} at {AreaName()}.");
                    break;
            }

            _target = null;
            Brain.Leave();
        }

        /// <summary>What it could take from <paramref name="cell"/>, or null.</summary>
        private GameObject CrateOn(Vector2Int cell)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null
                || !tiles.CurrentMap.TryGetTileLocation(TileLayer.FurnitureBase, new Vector3(cell.x, 0f, cell.y), out ITileLocation place))
            {
                return null;
            }

            foreach (PlacedTileObject placed in place.GetAllPlacedObject())
            {
                if (placed != null && MuleLoad.Takes(placed.gameObject, _controls.TakesAnything))
                {
                    return placed.gameObject;
                }
            }

            return null;
        }

        private string AreaName() =>
            SubSystems.TryGet(out AreaSubSystem areas) && areas.TryGetAreaForWorldPosition(transform.position, out AreaRecord area)
            && !string.IsNullOrWhiteSpace(area.DisplayName)
                ? area.DisplayName.Trim()
                : "an unknown place";

        /// <summary>Notices that it is stuck, and that it no longer is.</summary>
        private void WatchTheWay(in NpcSenses senses, Vector2Int here, in DeliveryBeacon beacon, NpcNavigator navigator)
        {
            if (senses.PathFailed)
            {
                // The search says whether there is a way at all; stuck with one means something stands in it.
                bool way = !navigator.TryFindPath(NavMode.Walker, here, beacon.Cell, _path, out NavResult result, false, OpensDoor)
                    || result == NavResult.Found;
                _stuckAt = senses.Position;
                GetStuck(way ? MuleMode.Blocked : MuleMode.Unreachable, senses.Now);
            }
            else if (Brain.Trouble != MuleMode.Ready && (senses.Position - _stuckAt).sqrMagnitude > ClearDistance * ClearDistance)
            {
                Brain.Trouble = MuleMode.Ready;
                _sighs = 0;
            }
        }

        private void GetStuck(MuleMode why, float now)
        {
            Brain.Trouble = why;
            if (now < _nextSigh)
            {
                return;
            }

            _nextSigh = now + SighSeconds;
            _sighs++;
            MuleSounds.Play(_sighs % SighsUntilAnnoyed == 0 ? MuleSounds.Annoyed : MuleSounds.Sigh, transform.position);
        }

        private void PayForDriving(Vector3 position)
        {
            if (_last is { } last && _controls.IsOn)
            {
                Vector3 driven = position - last;
                driven.y = 0f;
                _controls.Cell.ServerDrive(driven.magnitude);
            }

            _last = position;
        }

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

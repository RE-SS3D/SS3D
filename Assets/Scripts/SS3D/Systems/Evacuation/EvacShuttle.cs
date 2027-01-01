using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// Server: flies one emergency shuttle by the clock <see cref="EvacStateMachine"/> keeps, or the cargo shuttle by its own. Its owner calls one of
    /// <see cref="FlyIn"/>, <see cref="Hold"/> and <see cref="Leave"/> each network tick.
    /// </summary>
    internal sealed class EvacShuttle
    {
        /// <summary>
        /// After a jump to another place the grid's speed is that jump's for a tick, and docking takes the speed over: it
        /// waits these ticks.
        /// </summary>
        private const int SettlingTicks = 3;

        private const float RetrySeconds = 1f;

        /// <summary>
        /// How far out it still covers nothing of the place it docks at (longer than the hull): whoever is there leaves
        /// before its deck comes under them, which would make them passengers.
        /// </summary>
        private const float ClearFrom = 20f;
        private const float ClearEverySeconds = 0.5f;

        private readonly EvacShuttleParts _parts;
        private readonly EvacDockClearing _clearing;
        private readonly EvacHatch _hatch;
        private readonly Vector3 _outward;

        /// <summary>How long docking takes from the standoff.</summary>
        private readonly float _dockSeconds;

        /// <summary>How far out it is, and how fast it comes in, while it flies.</summary>
        private float _distance = EvacShuttleRoute.FarDistance;
        private float _speed;

        private float _wait;
        private float _clearWait;
        private int _settling;
        private bool _hatchFreed;

        /// <summary>It stands at its place against an airlock whose floor is gone, which it can't dock at.</summary>
        private bool _standing;
        private bool _leaving;
        private float _leftSeconds;
        private int _joltWait;
        private Vector3 _joltToward;

        public EvacShuttle(EvacShuttleParts parts)
        {
            _parts = parts;
            _clearing = new EvacDockClearing(parts);
            _hatch = new EvacHatch(parts);
            Drive = parts.Grid.GetComponent<ShuttleDrive>();
            Vector2Int outward = TileHelper.CoordinateDifferenceInFrontFacingDirection(parts.Dock.Outward);
            _outward = new Vector3(outward.x, 0f, outward.y);
            GridFrame standOff = new(parts.Place.Position + (_outward * EvacShuttleRoute.StandOff), parts.Place.Yaw);
            _dockSeconds = GridDocking.SecondsToDock(standOff, parts.Place);
            parts.Grid.ServerBoundFor = parts.Place;
        }

        public ShuttleGrid Grid => _parts.Grid;

        public ShuttleDrive Drive { get; }

        /// <summary>A jump knocks down whoever isn't in a seat.</summary>
        public bool ThrowsPeople { get; set; } = true;

        /// <summary>Its tiles all stand. It doesn't dock before.</summary>
        public bool Built { get; set; }

        /// <summary>The crew can board: it is docked, or stands there against an airlock whose floor is gone.</summary>
        public bool AtDock { get; private set; }

        /// <summary>On its way, <paramref name="secondsLeft"/> before it is to be docked.</summary>
        public void FlyIn(float secondsLeft, float tickSeconds)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            float untilDocking = secondsLeft - _dockSeconds;
            if (untilDocking <= 0f)
            {
                // It can be there a moment early, and is still recalled then: nobody boards yet.
                Hold(tickSeconds, boarding: false);
                return;
            }

            _hatch.SetBolted(true);
            Grid.ServerBoundFor = _parts.Place;
            if (!Built)
                return;

            _clearWait -= tickSeconds;
            _speed = EvacShuttleRoute.SpeedBefore(untilDocking);
            Put(EvacShuttleRoute.DistanceBefore(untilDocking));
            Jolt();
        }

        /// <summary>At the dock, or getting there: whatever undoes it, it docks again. The hatch opens once it is <paramref name="boarding"/>.</summary>
        public void Hold(float tickSeconds, bool boarding = true)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            if (_standing || Grid.ServerDockPhase == DockPhase.Docked)
            {
                _speed = 0f;
                SetDrive(ShuttleDriveState.Off);
                if (boarding)
                    OpenUp();
            }

            if (Grid.ServerDockPhase != DockPhase.Free || !Built)
                return;

            _wait -= tickSeconds;
            if (_settling > 0)
                _settling--;
            else if (_wait <= 0f)
                Dock();
        }

        /// <summary>
        /// Away from the dock, or back from wherever it was on its way in, <paramref name="untilCentCom"/> seconds before it is
        /// there; a recalled one never is.
        /// </summary>
        public void Leave(float untilCentCom, float tickSeconds)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            if (!_leaving)
            {
                _leaving = true;
                AtDock = false;
                Grid.ServerBoundFor = null;
                if (Grid.ServerDockPhase != DockPhase.Free)
                {
                    GridFrame now = Grid.Shown;
                    _distance = Grid.ServerDockPhase == DockPhase.Docked ? 0f
                        : Mathf.Max(0f, Vector3.Dot(now.Position - _parts.Place.Position, _outward));
                    _speed = Grid.ServerDockPhase == DockPhase.DrawnIn ? Mathf.Max(0f, -Vector3.Dot(now.Velocity, _outward)) : 0f;
                    Grid.ServerUndock();
                }
            }

            _leftSeconds += tickSeconds;
            _hatch.HoldShut();
            Grid.ServerSetFrame(At(EvacShuttleRoute.DistanceAfter(_leftSeconds, _distance, _speed)), _parts.Place.Yaw);
            SetDrive(EvacShuttleRoute.DriveAfter(_leftSeconds, _distance, _speed, untilCentCom));
            Jolt();
        }

        /// <summary>At CentCom, for a shuttle that goes back and forth: the next <see cref="FlyIn"/> is a trip of its own.</summary>
        public void ComeAbout()
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            _distance = EvacShuttleRoute.FarDistance;
            _speed = 0f;
            _wait = 0f;
            _clearWait = 0f;
            _settling = 0;
            _hatchFreed = false;
            _standing = false;
            _leaving = false;
            _leftSeconds = 0f;
            AtDock = false;
            Grid.ServerBoundFor = null;
        }

        /// <summary>
        /// Whether <paramref name="thing"/> is over the shuttle's floor, its doorway included: by whoever or whatever holds it at
        /// the outermost, so also in a pocket or a closet.
        /// </summary>
        public bool IsAboard(Component thing)
        {
            if (thing == null || Grid == null)
                return false;

            Component outermost = thing;
            for (Item item = thing.GetComponent<Item>(); item != null && item.Container != null;)
            {
                AttachedContainer container = item.Container;
                Item holder = container.GetComponentInParent<Item>();
                item = holder != item ? holder : null;
                outermost = item != null ? item : container.GetComponentInParent<Entity>() is { } carrier ? carrier : container;
            }

            Vector3 at = outermost.TryGetComponent(out BodyDraggable body) ? body.FootprintPosition : outermost.transform.position;
            return Grid.HasDeckUnder(at);
        }

        /// <summary>Departure: shuts the hatch and takes in who stands in it, so ask <see cref="IsAboard"/> after it.</summary>
        public void ShutHatch() => _hatch.HoldShut();

        public void Remove()
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            if (Grid != null && Grid.IsSpawned)
                Grid.ServerDespawn();
        }

        /// <summary>Its engines' state, and what a jump does to those aboard.</summary>
        private void SetDrive(ShuttleDriveState state)
        {
            ShuttleDriveState before = Drive.State;
            if (before == state)
                return;

            Drive.ServerSet(state);
            if (ThrowsPeople && ShuttleDrive.IsJump(before, state))
            {
                // They fall behind as it goes in, and forward as it comes out.
                _joltToward = state == ShuttleDriveState.Hyperspace ? -Drive.Heading : Drive.Heading;
                _joltWait = SettlingTicks;
            }
        }

        /// <summary>Those aboard fall once the jump's own tick is over, where they are then.</summary>
        private void Jolt()
        {
            if (_joltWait > 0 && --_joltWait == 0)
                HyperspaceJolt.ServerApply(Grid, _joltToward);
        }

        private Vector3 At(float distance) => _parts.Place.Position + (_outward * distance);

        private void Put(float distance)
        {
            if (distance <= ClearFrom && (_distance > ClearFrom || _clearWait <= 0f))
            {
                _clearWait = ClearEverySeconds;
                _clearing.Clear();
            }

            _distance = distance;
            Grid.ServerSetFrame(At(distance), _parts.Place.Yaw);
            SetDrive(EvacShuttleRoute.DriveAt(distance));
        }

        private void Dock()
        {
            _clearing.Clear();
            switch (Grid.ServerDock(_parts.Hatch, _parts.Dock))
            {
                case DockRefusal.None:
                    break;
                case DockRefusal.OutOfReach:
                    // An admin cut the flight short, or the build took longer than it.
                    Put(EvacShuttleRoute.StandOff);
                    _settling = SettlingTicks;
                    break;
                case DockRefusal.NoPort:
                    // Somebody blew up the airlock's floor. It stands there all the same.
                    _standing = true;
                    _distance = 0f;
                    Grid.ServerSetFrame(At(0f), _parts.Place.Yaw);
                    _wait = RetrySeconds;
                    break;
                default:
                    _wait = RetrySeconds;
                    break;
            }
        }

        private void OpenUp()
        {
            if (_hatchFreed)
                return;

            _hatchFreed = true;
            AtDock = true;

            // Whoever walked in under it while it was drawn in.
            _clearing.Clear();
            _hatch.SetBolted(false);
        }
    }
}

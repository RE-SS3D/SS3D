using SS3D.Core;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Navigation;
using SS3D.Utils;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: moves a creature along tile paths (npcs.md §4, §8): a flyer at hover height, a walker on the floor
    /// (<see cref="NavMode.Walker"/>, <see cref="NavMode.Roller"/>), which never flies straight at something it found no path to. Paths come from
    /// <see cref="NpcNavigator"/>; the next steps are re-read every tick, so a door shutting in front of it makes it look
    /// for another way. A pet or a rat steps tile to tile instead (<see cref="NpcIntent.Local"/>), with no path search.
    /// Moves a kinematic body, which the NetworkTransform sends to clients.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class NpcMover : MonoBehaviour, IFlingTarget, IDeckRestHeight
    {
        /// <summary>Re-path when the goal has moved this far (tiles) from where the path ends.</summary>
        private const int GoalDriftTiles = 2;

        /// <summary>A chase re-paths this often (s), so it follows a target that turns a corner.</summary>
        private const float ChaseRepathSeconds = 1.5f;

        /// <summary>Steps ahead re-read each tick.</summary>
        private const int LookAhead = 2;

        /// <summary>No path, but this close (tiles) and in plain view: fly straight at it.</summary>
        private const float StraightFlightTiles = 3f;

        private const float StuckWindowSeconds = 1.5f;
        private const float StuckProgress = 0.2f;
        private const int StucksBeforeFail = 3;

        private const float NodeReached = 0.25f;
        /// <summary>One to a tile, as in SS13: how close two creatures' middles may get (m).</summary>
        private const float SeparationDistance = 1f;

        /// <summary>A standing person's share of the distance kept from them (m); it bites from further off than this.</summary>
        private const float PersonRadius = 0.3f;

        /// <summary>How fast overlapping creatures ease apart (m/s).</summary>
        private const float SeparationSpeed = 1.5f;

        /// <summary>
        /// Others further than this (m, flat) can't touch one tick's move, so they aren't gathered: the separation plus well
        /// over a tick's step at any speed. Gathering everyone made the crowd cost grow with the square of the count.
        /// </summary>
        private const float CrowdReach = SeparationDistance + 1f;
        private const float HeightSpeed = 1.5f;

        /// <summary>It swings round in about this long (s), easing in and out, and never faster than this (degrees/s).</summary>
        private const float TurnSeconds = 0.25f;
        private const float MaxTurnSpeed = 270f;

        /// <summary>Closer than this (m) it watches whoever it hunts; further off it looks where it's going.</summary>
        private const float WatchDistance = 2.5f;

        /// <summary>How fast its nose and tail back out of a wall they swung into (m/s).</summary>
        private const float TrimSpeed = 1f;

        /// <summary>A stunned creature sinks this far (npcs.md §2).</summary>
        private const float StunDrop = 0.3f;

        /// <summary>A pet's tail chase: one full turn in this long (s).</summary>
        private const float SpinSeconds = 1.2f;

        /// <summary>How fast a thrown creature slows in space, per second, as <c>FurnitureShove</c>.</summary>
        private const float SpaceDecay = 0.2f;

        /// <summary>Substep limit while flying fast, metres: less than half a tile, so a throw never jumps over a shut door.</summary>
        private const float MaxFlingStep = 0.4f;

        private const float StopFlingSpeed = 0.05f;

        /// <summary>What straight flight must see clear past: walls and solid props.</summary>
        private static int SightMask => LayerMask.GetMask("Default", "Walls");

        private readonly List<Vector2Int> _path = new();
        private readonly List<NpcCrowd.Body> _crowd = new();
        private bool _crowded;
        private int _id;
        private Rigidbody _body;
        private Transform _quarry;
        private System.Func<Vector2Int, bool> _isOpen;
        private System.Func<Vector2Int, bool> _isFlyerOpen;
        private System.Func<Vector2Int, Vector2Int, bool> _isSealed;
        private NpcNavigator _openNavigator;
        private Vector3 _fling;
        private float _flingDecay;
        private float _turnVelocity;
        private NpcProfile _profile;
        private int _pathIndex;
        private Vector2Int _pathGoal;
        private float _lastRepath = float.NegativeInfinity;
        private bool _needsPath;
        private bool _straight;

        /// <summary>It asked for a path and has no answer yet; a roller's long search takes several ticks.</summary>
        private bool _searching;

        /// <summary>The path was searched breaking through doors and windows (while it hunts someone).</summary>
        private bool _breaksThrough;
        private bool _hasObstacle;
        private Vector2Int _obstacle;

        private NpcIntent _intent;
        private Vector3? _drive;
        private Vector3 _driveLook;
        private bool _lowHover;
        private float _spinLeft;

        private Vector3 _movedTo;
        private float _movedAt = float.NegativeInfinity;

        private Vector3 _stuckFrom;
        private float _stuckSince;
        private int _stucks;

        /// <summary>No way to the goal: set by a failed search or by getting stuck; the brain reads and clears it.</summary>
        public bool PathFailed { get; private set; }

        /// <summary>The last search found no way to the goal at all; false when it is only held up on one.</summary>
        public bool HasNoWay { get; private set; }

        public Vector3 Velocity { get; private set; }

        /// <summary>
        /// Server: where its last step put it. The body only gets there at the next physics step, and on a slow frame several
        /// ticks run before one: going by the body, each of them would start from the same spot and undo the one before.
        /// </summary>
        public Vector3 Position => _movedAt == Time.fixedTime ? _movedTo : _body.position;

        /// <summary>Server: a mass driver threw it and it hasn't come to rest yet.</summary>
        public bool IsFlung => _fling != Vector3.zero;

        private bool IsRoller => _profile.NavMode == NavMode.Roller;

        private bool IsWalker => _profile.NavMode != NavMode.Flyer;

        public bool ServerFling(Vector3 velocity, float decayRate)
        {
            if (_profile == null || (TryGetComponent(out NpcHealth health) && health.IsDead))
            {
                return false;
            }

            _fling = Flat(velocity);
            _flingDecay = decayRate;
            return _fling != Vector3.zero;
        }

        /// <summary>The door or window it waits at to bite through, if any (npcs.md §5).</summary>
        public bool TryGetObstacle(out Vector2Int cell)
        {
            cell = _obstacle;
            return _hasObstacle;
        }

        /// <summary>What it was biting turned out unbreakable: give up on this way, as when no path is found.</summary>
        public void GiveUpOnObstacle()
        {
            _hasObstacle = false;
            PathFailed = true;
        }

        /// <summary>Server: the shut doors it can open (<see cref="INpcMind.OpensDoor"/>); null, none.</summary>
        public System.Func<Vector2Int, bool> OpensDoor { get; set; }

        /// <summary>Server: how fast it goes, of its profile's speed: a MULEbot's motor wires.</summary>
        public float SpeedScale { get; set; } = 1f;

        /// <summary>Server: people in its way don't stop it (a MULEbot whose obstacle detection is cut).</summary>
        public bool IgnoresPeople { get; set; }

        public void Init(NpcProfile profile)
        {
            _profile = profile;
            _body = GetComponent<Rigidbody>();
            _id = GetComponent<NpcActor>().ObjectId;
            _body.isKinematic = true;
            _body.useGravity = false;
        }

        public bool ConsumePathFailed()
        {
            bool failed = PathFailed;
            PathFailed = false;
            return failed;
        }

        /// <summary>The brain's latest wish; <paramref name="lowHover"/> while it bites someone lying on the floor.
        /// <paramref name="quarry"/> is whoever it's after, followed between the brain's decisions while it sees them.</summary>
        public void SetIntent(in NpcIntent intent, bool lowHover, Transform quarry)
        {
            bool goalChanged = intent.HasGoal != _intent.HasGoal
                || (intent.HasGoal && (TileCoord(intent.Goal) - _pathGoal).sqrMagnitude > GoalDriftTiles * GoalDriftTiles);
            _intent = intent;
            _lowHover = lowHover;
            _quarry = intent.State == NpcBrainState.Chase ? quarry : null;
            if (intent.Spin)
            {
                _spinLeft = 360f;
            }

            if (goalChanged)
            {
                _needsPath = true;
            }
        }

        /// <summary>
        /// Server: a player moves it, at this velocity (planar, m/s), in place of any intent; null hands it back to the brain.
        /// Walls, other bodies and the hover height hold as before.
        /// </summary>
        public void SetDrive(Vector3? velocity)
        {
            _drive = velocity;
            if (velocity is not { sqrMagnitude: < 0.0001f })
            {
                _driveLook = Vector3.zero;
            }
        }

        /// <summary>Server: while a player holds it still, it turns to look that way.</summary>
        public void LookToward(Vector3 way) => _driveLook = Flat(way);

        /// <summary>Server, every network tick, or every few with a longer <paramref name="deltaTime"/> (an unwatched bot).</summary>
        public void Step(float now, float deltaTime, NpcNavigator navigator, bool stunned, bool dead)
        {
            Vector3 position = Position;
            if (dead)
            {
                _fling = Vector3.zero;
                StepCorpse(deltaTime, navigator);
                return;
            }

            if (IsFlung)
            {
                StepFlung(deltaTime, navigator, stunned);
                return;
            }

            if (_quarry != null)
            {
                _intent.Goal = _quarry.position;
            }

            Vector3 velocity = Vector3.zero;
            _hasObstacle = false;
            if (_drive.HasValue)
            {
                velocity = stunned ? Vector3.zero : _drive.Value;
            }
            else if (_intent.HasGoal && !stunned)
            {
                velocity = _intent.Local ? StepLocal(deltaTime, position, navigator) : Steer(now, deltaTime, position, navigator);
            }

            if (stunned)
            {
                _spinLeft = 0f;
            }
            else if (_spinLeft > 0f && velocity.sqrMagnitude < 0.0001f)
            {
                Spin(deltaTime);
            }
            else
            {
                _spinLeft = 0f;
                Face(velocity, deltaTime);
            }

            // A walker stays on the floor (Pitfall: floors at other heights need the floor's height read).
            float hover = IsWalker ? FloorAt(position) : (_lowHover ? _profile.LowHoverHeight : _profile.HoverHeight) - (stunned ? StunDrop : 0f);
            Vector3 carry = BodyCarriers.MoveAt(new Vector3(position.x, IsWalker ? hover : position.y, position.z),
                uint.MaxValue, deltaTime, centred: true);
            GatherCrowd(deltaTime);
            Vector3 next = NpcCrowd.Keep(position, position + (velocity * deltaTime) + carry, _crowd, out _crowded);
            System.Func<Vector2Int, bool> isOpen = IsOpen(navigator);
            next = NpcClearance.Keep(next, _body.rotation * Vector3.forward, _profile.BodyRadius, TrimSpeed * deltaTime,
                isOpen, _isSealed, position);

            next.y = Mathf.MoveTowards(position.y, hover, HeightSpeed * deltaTime);
            Velocity = (next - position) / Mathf.Max(deltaTime, 0.0001f);
            MoveTo(next);
            TrackStuck(now, next);
        }

        /// <summary>Thrown by a mass driver: flies on into space past open doorways, stopping at walls, shut doors and glass panes.</summary>
        private void StepFlung(float deltaTime, NpcNavigator navigator, bool stunned)
        {
            Vector3 position = Position;
            float decay = navigator.HasFloor(position) ? _flingDecay : SpaceDecay;
            Vector3 total = _fling * deltaTime;
            _fling *= Mathf.Exp(-decay * deltaTime);
            if (_fling.sqrMagnitude < StopFlingSpeed * StopFlingSpeed)
            {
                _fling = Vector3.zero;
            }

            IsOpen(navigator);
            Vector3 current = position;
            int steps = Mathf.Max(1, Mathf.CeilToInt(total.magnitude / MaxFlingStep));
            Vector3 chunk = total / steps;
            for (int i = 0; i < steps; i++)
            {
                Vector3 wanted = current + chunk;
                Vector2Int fromCell = TileCoord(current);
                Vector2Int toCell = TileCoord(wanted);
                if (toCell != fromCell && !_isFlyerOpen(toCell))
                {
                    _fling = Vector3.zero;
                    break;
                }

                Vector3 kept = NpcClearance.Keep(wanted, _body.rotation * Vector3.forward, _profile.BodyRadius, 0f,
                    _isFlyerOpen, _isSealed, current);
                if (chunk.sqrMagnitude > 1e-6f && Vector3.Dot(Flat(kept - current), chunk) < chunk.sqrMagnitude * 0.1f)
                {
                    current = kept;
                    _fling = Vector3.zero;
                    break;
                }

                current = kept;
            }

            float hover = IsWalker ? FloorAt(current) : (_lowHover ? _profile.LowHoverHeight : _profile.HoverHeight) - (stunned ? StunDrop : 0f);
            current.y = Mathf.MoveTowards(position.y, hover, HeightSpeed * deltaTime);
            Velocity = (current - position) / Mathf.Max(deltaTime, 0.0001f);
            MoveTo(current);
        }

        private Vector3 Steer(float now, float deltaTime, Vector3 position, NpcNavigator navigator)
        {
            Vector2Int here = TileCoord(position);
            Vector2Int goal = TileCoord(_intent.Goal);
            bool chasing = _intent.TargetId >= 0;
            if (_needsPath || (chasing && now - _lastRepath >= ChaseRepathSeconds) || !NextStepsOpen(here, navigator))
            {
                Repath(now, here, goal, position, navigator);
            }
            else
            {
                _searching = false;
            }

            // Its mind keeps sending it, so it stands still itself: until it knows the way, and while there is none.
            if (IsRoller && (_searching || HasNoWay))
            {
                return Vector3.zero;
            }

            float speed = (_intent.Hurry ? _profile.ChaseSpeed : _profile.CruiseSpeed) * SpeedScale;
            Vector3 aim;
            if (_straight || _pathIndex >= _path.Count)
            {
                // Last stretch: to the goal itself, stopping short of a person so it bites rather than shoves.
                aim = _intent.Goal;
                float stopAt = chasing ? _profile.BiteReach * 0.6f : 0f;
                Vector3 flat = Flat(aim - position);
                if (flat.magnitude <= stopAt)
                {
                    return Vector3.zero;
                }

                if (chasing)
                {
                    aim -= flat.normalized * stopAt;
                }
            }
            else if (_breaksThrough && !navigator.IsPassableNow(_profile.NavMode, _path[_pathIndex]))
            {
                // A closed door or a window next on the way: wait on the tile before it and bite (npcs.md §5).
                _hasObstacle = true;
                _obstacle = _path[_pathIndex];
                aim = navigator.ToWorld(_pathIndex > 0 ? _path[_pathIndex - 1] : here);
                if (Flat(aim - position).magnitude <= NodeReached)
                {
                    return Vector3.zero;
                }
            }
            else if (OpensDoor != null && navigator.IsDoorNow(_path[_pathIndex])
                && !navigator.IsPassableNow(_profile.NavMode, _path[_pathIndex]))
            {
                // A door it can open, still shut: wait on the tile before it for it to slide (bots.md §2).
                aim = navigator.ToWorld(_pathIndex > 0 ? _path[_pathIndex - 1] : here);
                if (Flat(aim - position).magnitude <= NodeReached)
                {
                    return Vector3.zero;
                }
            }
            else
            {
                aim = navigator.ToWorld(_path[_pathIndex]);

                // Another may be on the tile, itself held off by the rest: whoever is that near has passed it, or they all jam.
                if (Flat(aim - position).magnitude <= (_crowded ? SeparationDistance : NodeReached))
                {
                    _pathIndex++;
                }
            }

            Vector3 toward = Flat(aim - position);
            float distance = toward.magnitude;
            return distance < 0.01f ? Vector3.zero : toward * (Mathf.Min(speed, distance / Mathf.Max(deltaTime, 0.0001f)) / distance);
        }

        /// <summary>
        /// Straight to the neighbouring tile the brain chose; running off, on to the next tile away from the danger each time
        /// it gets there, between the brain's decisions. Stops where the tile turned out blocked.
        /// </summary>
        private Vector3 StepLocal(float deltaTime, Vector3 position, NpcNavigator navigator)
        {
            Vector2Int goal = TileCoord(_intent.Goal);
            Vector3 aim = navigator.ToWorld(goal);
            if (Flat(aim - position).magnitude <= NodeReached)
            {
                if (!_intent.AwayFromDanger
                    || !NpcLocalStep.TryStepAway(navigator.Walkers, goal, _intent.Danger, avoidDoors: false, out Vector2Int next))
                {
                    return Vector3.zero;
                }

                _intent.Goal = navigator.ToWorld(next);
                aim = _intent.Goal;
            }
            else if (!navigator.IsPassableNow(_profile.NavMode, goal)
                || NpcLocalStep.IsSealedStep(navigator.Walkers, TileCoord(position), goal))
            {
                // A locker dragged in, a door shut, a glass pane put up: the brain picks another way at its next think.
                PathFailed = true;
                _intent.HasGoal = false;
                return Vector3.zero;
            }

            float speed = (_intent.Hurry ? _profile.ChaseSpeed : _profile.CruiseSpeed) * SpeedScale;
            Vector3 toward = Flat(aim - position);
            float distance = toward.magnitude;
            return distance < 0.01f ? Vector3.zero : toward * (Mathf.Min(speed, distance / Mathf.Max(deltaTime, 0.0001f)) / distance);
        }

        private void Spin(float deltaTime)
        {
            float turn = Mathf.Min(_spinLeft, 360f / SpinSeconds * deltaTime);
            _spinLeft -= turn;
            _turnVelocity = 0f;
            _body.MoveRotation(Quaternion.Euler(0f, _body.rotation.eulerAngles.y + turn, 0f));
        }

        private void Repath(float now, Vector2Int here, Vector2Int goal, Vector3 position, NpcNavigator navigator)
        {
            // Only a hunt breaks through, and only for a creature that bites through things: a wandering carp leaves doors alone.
            bool breaksThrough = _intent.TargetId >= 0 && _profile.BreaksObstacles;
            _searching = !navigator.TryFindPath(_profile.NavMode, here, goal, _path, out NavResult result, breaksThrough, OpensDoor);
            if (_searching)
            {
                return; // Out of budget this tick: keep the old path and ask again next tick.
            }

            _breaksThrough = breaksThrough;

            _needsPath = false;
            _lastRepath = now;
            _pathIndex = 0;
            _pathGoal = goal;
            _straight = false;
            HasNoWay = result != NavResult.Found;
            if (result == NavResult.Found)
            {
                return;
            }

            // No way round: fly straight only when it's close and nothing solid is between. A walker can't.
            if (IsWalker)
            {
                PathFailed = true;
                return;
            }

            Vector3 eye = position;
            Vector3 aim = new(_intent.Goal.x, position.y, _intent.Goal.z);
            bool worthTrying = _intent.TargetId >= 0 || navigator.IsPassableNow(_profile.NavMode, goal);
            if (worthTrying && Flat(aim - eye).magnitude <= StraightFlightTiles && LineOfSight.HasLineOfSightInto(eye, aim, SightMask))
            {
                _straight = true;
                return;
            }

            PathFailed = true;
        }

        private bool NextStepsOpen(Vector2Int here, NpcNavigator navigator)
        {
            for (int i = _pathIndex; i < _path.Count && i < _pathIndex + LookAhead; i++)
            {
                if (NpcLocalStep.IsSealedStep(navigator.Walkers, i > 0 ? _path[i - 1] : here, _path[i]))
                {
                    return false;
                }

                if (!navigator.IsPassableNow(_profile.NavMode, _path[i], OpensDoor)
                    && !(_breaksThrough && navigator.IsBreakableNow(_profile.NavMode, _path[i])))
                {
                    return false;
                }
            }

            return true;
        }

        private void GatherCrowd(float deltaTime)
        {
            _crowd.Clear();
            if (!_profile.Solid)
            {
                return; // A rat runs between feet and shares tiles (npcs.md §8).
            }

            Vector3 here = Position;
            IReadOnlyList<NpcActor> others = SceneRegistry<NpcActor>.All;
            for (int i = 0; i < others.Count; i++)
            {
                NpcActor other = others[i];
                if (other == null || other.transform == transform)
                {
                    continue;
                }

                Vector3 there = other.SteppedPosition;
                float dx = there.x - here.x;
                float dz = there.z - here.z;
                if ((dx * dx) + (dz * dz) < CrowdReach * CrowdReach && !other.IsDead && other.Profile != null && other.Profile.Solid)
                {
                    _crowd.Add(new NpcCrowd.Body(there, SeparationDistance, SeparationSpeed * deltaTime, _id < other.ObjectId));
                }
            }

            if (IgnoresPeople)
            {
                return;
            }

            foreach (HumanoidLivingController person in BodySoftContact.Bodies)
            {
                // One lying down is flown over.
                if (person != null && person.StandsForContact)
                {
                    _crowd.Add(new NpcCrowd.Body(person.transform.position, _profile.BodyRadius + PersonRadius, 0f, true));
                }
            }
        }

        private System.Func<Vector2Int, bool> IsOpen(NpcNavigator navigator)
        {
            if (_openNavigator != navigator)
            {
                _openNavigator = navigator;
                _isOpen = cell => navigator.IsPassableNow(_profile.NavMode, cell);
                _isFlyerOpen = cell => navigator.IsPassableNow(NavMode.Flyer, cell);
                _isSealed = navigator.IsSealedNow;
            }

            return _isOpen;
        }

        private void MoveTo(Vector3 position)
        {
            _movedTo = position;
            _movedAt = Time.fixedTime;
            _body.MovePosition(position);
        }

        private void TrackStuck(float now, Vector3 position)
        {
            // Waiting behind another for a turn at the same person, or biting a door, is not being stuck.
            if (!_intent.HasGoal || _intent.WantsBite || _hasObstacle || (_crowded && _intent.TargetId >= 0))
            {
                _stuckFrom = position;
                _stuckSince = now;
                _stucks = 0;
                return;
            }

            if (IsRoller && _searching)
            {
                _stuckSince = now; // Standing still to find the way isn't being stuck either, but doesn't end it.
                return;
            }

            if (now - _stuckSince < StuckWindowSeconds)
            {
                return;
            }

            if (Flat(position - _stuckFrom).magnitude < StuckProgress)
            {
                _stucks++;
                _needsPath = true;
                if (_stucks >= StucksBeforeFail)
                {
                    _stucks = 0;
                    PathFailed = true;
                }
            }
            else
            {
                _stucks = 0;
            }

            _stuckFrom = position;
            _stuckSince = now;
        }

        /// <inheritdoc />
        public float DeckRestHeight => IsWalker || _profile == null ? 0f : _profile.CorpseHeight;

        /// <summary>The top of a conveyor belt or the like it is on, or the deck, at y = 0.</summary>
        private static float FloorAt(Vector3 position) => DeckSteps.TryGetTop(position, out float top) ? top : 0f;

        private void StepCorpse(float deltaTime, NpcNavigator navigator)
        {
            // Under gravity it sinks to the floor; in space it stays where it died (npcs.md §2).
            // By its transform, as a drag moves it: the body's own position lags that.
            Velocity = Vector3.zero;
            Vector3 position = transform.position;
            if (!navigator.HasFloor(position))
            {
                return;
            }

            float floor = FloorAt(position) + DeckRestHeight;
            if (position.y > floor)
            {
                transform.position = new Vector3(position.x, Mathf.MoveTowards(position.y, floor, 3f * deltaTime), position.z);
            }
        }

        private void Face(Vector3 velocity, float deltaTime)
        {
            Vector3 look = Flat(velocity);
            Vector3 toGoal = Flat(_intent.Goal - Position);
            if (_drive.HasValue)
            {
                look = look.sqrMagnitude < 0.0001f ? _driveLook : look;
            }
            else if (_hasObstacle)
            {
                look = Flat(new Vector3(_obstacle.x, 0f, _obstacle.y) - Position);
            }
            else if (_intent.TargetId >= 0 && _intent.HasGoal && (toGoal.magnitude <= WatchDistance || look.sqrMagnitude < 0.0001f))
            {
                look = toGoal;
            }
            else if (_intent.State == NpcBrainState.Scurry && look.sqrMagnitude < 0.0001f)
            {
                look = Flat(_intent.Danger - Position); // Cornered: it faces what it runs from.
            }

            float yaw = _body.rotation.eulerAngles.y;
            float wanted = look.sqrMagnitude < 0.0001f ? yaw : Quaternion.LookRotation(look, Vector3.up).eulerAngles.y;
            yaw = Mathf.SmoothDampAngle(yaw, wanted, ref _turnVelocity, TurnSeconds, MaxTurnSpeed, deltaTime);
            _body.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
        }

        private static Vector2Int TileCoord(Vector3 world) => SS3D.Systems.Tile.TileCoord.At(world, SS3D.Systems.Tile.TileMapRegistry.StationId).Grid;

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}

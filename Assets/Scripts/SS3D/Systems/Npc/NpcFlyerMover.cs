using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Navigation;
using SS3D.Utils;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: flies a creature along tile paths at hover height (npcs.md §4). Paths come from <see cref="NpcNavigator"/>;
    /// the next steps are re-read every tick, so a door shutting in front of it makes it look for another way. Moves a
    /// kinematic body, which the NetworkTransform sends to clients.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class NpcFlyerMover : MonoBehaviour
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

        /// <summary>What straight flight must see clear past: walls and solid props.</summary>
        private static int SightMask => LayerMask.GetMask("Default", "Walls");

        private readonly List<Vector2Int> _path = new();
        private readonly List<NpcCrowd.Body> _crowd = new();
        private bool _crowded;
        private int _id;
        private Rigidbody _body;
        private Transform _quarry;
        private System.Func<Vector2Int, bool> _isOpen;
        private NpcNavigator _openNavigator;
        private float _turnVelocity;
        private NpcProfile _profile;
        private int _pathIndex;
        private Vector2Int _pathGoal;
        private float _lastRepath = float.NegativeInfinity;
        private bool _needsPath;
        private bool _straight;

        /// <summary>The path was searched breaking through doors and windows (while it hunts someone).</summary>
        private bool _breaksThrough;
        private bool _hasObstacle;
        private Vector2Int _obstacle;

        private NpcIntent _intent;
        private bool _lowHover;

        private Vector3 _stuckFrom;
        private float _stuckSince;
        private int _stucks;

        /// <summary>No way to the goal: set by a failed search or by getting stuck; the brain reads and clears it.</summary>
        public bool PathFailed { get; private set; }

        public Vector3 Velocity { get; private set; }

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
            if (goalChanged)
            {
                _needsPath = true;
            }
        }

        /// <summary>Server, every network tick.</summary>
        public void Step(float now, float deltaTime, NpcNavigator navigator, bool stunned, bool dead)
        {
            Vector3 position = _body.position;
            if (dead)
            {
                StepCorpse(deltaTime, navigator);
                return;
            }

            if (_quarry != null)
            {
                _intent.Goal = _quarry.position;
            }

            Vector3 velocity = Vector3.zero;
            _hasObstacle = false;
            if (_intent.HasGoal && !stunned)
            {
                velocity = Steer(now, deltaTime, position, navigator);
            }

            if (!stunned)
            {
                Face(velocity, deltaTime);
            }

            GatherCrowd(deltaTime);
            Vector3 next = NpcCrowd.Keep(position, position + (velocity * deltaTime), _crowd, out _crowded);
            next = NpcClearance.Keep(next, _body.rotation * Vector3.forward, _profile.BodyRadius, TrimSpeed * deltaTime, IsOpen(navigator));

            float hover = (_lowHover ? _profile.LowHoverHeight : _profile.HoverHeight) - (stunned ? StunDrop : 0f);
            next.y = Mathf.MoveTowards(position.y, hover, HeightSpeed * deltaTime);
            Velocity = (next - position) / Mathf.Max(deltaTime, 0.0001f);
            _body.MovePosition(next);
            TrackStuck(now, next);
        }

        private Vector3 Steer(float now, float deltaTime, Vector3 position, NpcNavigator navigator)
        {
            Vector2Int here = TileCoord(position);
            Vector2Int goal = TileCoord(_intent.Goal);
            bool chasing = _intent.TargetId >= 0;
            if (_needsPath || (chasing && now - _lastRepath >= ChaseRepathSeconds) || !NextStepsOpen(navigator))
            {
                Repath(now, here, goal, position, navigator);
            }

            float speed = _intent.Hurry ? _profile.ChaseSpeed : _profile.CruiseSpeed;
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
            else
            {
                aim = navigator.ToWorld(_path[_pathIndex]);
                if (Flat(aim - position).magnitude <= NodeReached)
                {
                    _pathIndex++;
                }
            }

            Vector3 toward = Flat(aim - position);
            float distance = toward.magnitude;
            return distance < 0.01f ? Vector3.zero : toward * (Mathf.Min(speed, distance / Mathf.Max(deltaTime, 0.0001f)) / distance);
        }

        private void Repath(float now, Vector2Int here, Vector2Int goal, Vector3 position, NpcNavigator navigator)
        {
            // Only a hunt breaks through: a wandering carp leaves doors alone.
            bool breaksThrough = _intent.TargetId >= 0;
            if (!navigator.TryFindPath(_profile.NavMode, here, goal, _path, out NavResult result, breaksThrough))
            {
                return; // Out of budget this tick: keep the old path and ask again next tick.
            }

            _breaksThrough = breaksThrough;

            _needsPath = false;
            _lastRepath = now;
            _pathIndex = 0;
            _pathGoal = goal;
            _straight = false;
            if (result == NavResult.Found)
            {
                return;
            }

            // No way round: fly straight only when it's close and nothing solid is between.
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

        private bool NextStepsOpen(NpcNavigator navigator)
        {
            for (int i = _pathIndex; i < _path.Count && i < _pathIndex + LookAhead; i++)
            {
                if (!navigator.IsPassableNow(_profile.NavMode, _path[i])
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
            IReadOnlyList<NpcActor> others = SceneRegistry<NpcActor>.All;
            for (int i = 0; i < others.Count; i++)
            {
                NpcActor other = others[i];
                if (other != null && other.transform != transform && !other.IsDead)
                {
                    _crowd.Add(new NpcCrowd.Body(other.transform.position, SeparationDistance, SeparationSpeed * deltaTime,
                        _id < other.ObjectId));
                }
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
            }

            return _isOpen;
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

            float floor = _profile.CorpseHeight;
            if (position.y > floor)
            {
                transform.position = new Vector3(position.x, Mathf.MoveTowards(position.y, floor, 3f * deltaTime), position.z);
            }
        }

        private void Face(Vector3 velocity, float deltaTime)
        {
            Vector3 look = Flat(velocity);
            Vector3 toGoal = Flat(_intent.Goal - _body.position);
            if (_hasObstacle)
            {
                look = Flat(new Vector3(_obstacle.x, 0f, _obstacle.y) - _body.position);
            }
            else if (_intent.TargetId >= 0 && _intent.HasGoal && (toGoal.magnitude <= WatchDistance || look.sqrMagnitude < 0.0001f))
            {
                look = toGoal;
            }

            float yaw = _body.rotation.eulerAngles.y;
            float wanted = look.sqrMagnitude < 0.0001f ? yaw : Quaternion.LookRotation(look, Vector3.up).eulerAngles.y;
            yaw = Mathf.SmoothDampAngle(yaw, wanted, ref _turnVelocity, TurnSeconds, MaxTurnSpeed, deltaTime);
            _body.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
        }

        private static Vector2Int TileCoord(Vector3 world) => SS3D.Systems.Tile.TileCoord.At(world).Grid;

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}

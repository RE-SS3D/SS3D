using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// A hostile creature's decisions (npcs.md §3–§4), as a small state machine: wander, notice the nearest person in
    /// sight, chase and keep them, look where they were last seen, give up; badly hurt, swim off until healed. Plain C#, ticked by <see cref="NpcSubSystem"/>
    /// a few times a second; it never touches the scene, so EditMode tests drive it with made-up senses.
    /// </summary>
    public sealed class NpcBrain
    {
        /// <summary>
        /// Where to flee when the last try found no way: straight away first, nearer and nearer, then off to each side
        /// (degrees from straight away, share of <see cref="NpcBrainSettings.FleeDistance"/>). A carp cornered in a small room
        /// settles on the far side of it within a second or so.
        /// </summary>
        private static readonly (float Turn, float Reach)[] FleeTries =
        {
            (0f, 1f), (0f, 0.7f), (0f, 0.45f), (60f, 0.7f), (-60f, 0.7f), (60f, 0.45f), (-60f, 0.45f), (120f, 0.45f), (-120f, 0.45f),
        };

        private readonly NpcBrainSettings _settings;
        private readonly System.Random _random;
        private readonly Dictionary<int, float> _unreachableUntil = new();
        private readonly List<int> _expired = new();

        private NpcBrainState _state = NpcBrainState.Idle;
        private int _targetId = -1;
        private Vector3 _lastSeen;
        private float _searchUntil;
        private Vector3 _wanderGoal;
        private float _idleUntil;
        private bool _fleeing;
        private bool _hasThreat;
        private Vector3 _threat;
        private int _fleeTry;

        public NpcBrain(NpcBrainSettings settings, int seed)
        {
            _settings = settings;
            _random = new System.Random(seed);
        }

        public NpcBrainState State => _state;

        public int TargetId => _targetId;

        public NpcIntent Tick(in NpcSenses senses)
        {
            ForgetExpired(senses.Now);
            if (senses.IsDead)
            {
                _state = NpcBrainState.Dead;
                _targetId = -1;
                return Hold();
            }

            if (senses.IsStunned)
            {
                // Keeps its target: it picks the chase up again when the stun ends.
                _state = NpcBrainState.Stunned;
                return Hold();
            }

            bool wasFleeing = _fleeing;
            if (UpdateFleeing(senses))
            {
                return Flee(senses);
            }

            if (wasFleeing && senses.PathFailed)
            {
                // That failure was the way it fled by, not a way to its target.
                NpcSenses fresh = senses;
                fresh.PathFailed = false;
                return Tick(fresh);
            }

            if (_targetId >= 0)
            {
                return KeepTarget(senses);
            }

            if (TryPickTarget(senses, out NpcSeenTarget picked))
            {
                _targetId = picked.Id;
                _lastSeen = picked.Position;
                NpcIntent intent = Chase(senses, picked.Position, seen: true);
                intent.Aggro = true;
                return intent;
            }

            if (senses.WasHit && Horizontal(senses.Position, senses.HitFrom) <= _settings.LeashRange)
            {
                StartSearch(senses.HitFrom, senses.Now);
            }

            return _state == NpcBrainState.Search ? Search(senses) : Wander(senses);
        }

        private NpcIntent KeepTarget(in NpcSenses senses)
        {
            if (!senses.TargetStillValid || Horizontal(senses.Position, senses.TargetPosition) > _settings.LeashRange)
            {
                DropTarget();
                return Wander(senses);
            }

            if (senses.PathFailed)
            {
                // No way to them (behind a window, a closed door): leave them be for a while.
                _unreachableUntil[_targetId] = senses.Now + NpcBrainSettings.UnreachableSeconds;
                DropTarget();
                return Wander(senses);
            }

            if (TryFindSeen(senses.Seen, _targetId, out NpcSeenTarget target))
            {
                _lastSeen = target.Position;
                return Chase(senses, target.Position, seen: true);
            }

            if (_state != NpcBrainState.Search)
            {
                StartSearch(_lastSeen, senses.Now);
            }

            return Search(senses);
        }

        private NpcIntent Chase(in NpcSenses senses, Vector3 targetPosition, bool seen)
        {
            _state = NpcBrainState.Chase;
            return new NpcIntent
            {
                State = _state,
                HasGoal = true,
                Goal = targetPosition,
                Hurry = true,
                TargetId = _targetId,
                WantsBite = seen && Horizontal(senses.Position, targetPosition) <= _settings.BiteReach,
            };
        }

        /// <summary>
        /// /tg/ <c>ai_flee_while_injured</c>: starts at or below <see cref="NpcBrainSettings.FleeBelow"/> of its health and
        /// stops only once it's whole again.
        /// </summary>
        private bool UpdateFleeing(in NpcSenses senses)
        {
            if (!_fleeing && senses.HealthLost > 0f && 1f - senses.HealthLost <= _settings.FleeBelow)
            {
                _fleeing = true;
                _hasThreat = false;
                _fleeTry = 0;
            }
            else if (_fleeing && senses.HealthLost <= 0f)
            {
                _fleeing = false;
                _state = NpcBrainState.Idle;
            }

            return _fleeing;
        }

        /// <summary>
        /// Swims <see cref="NpcBrainSettings.FleeDistance"/> from whoever it hunted, or from what last hurt it, and drifts
        /// about out there while it heals. It keeps its target, and goes back for them once whole.
        /// </summary>
        private NpcIntent Flee(in NpcSenses senses)
        {
            if (_targetId >= 0 && senses.TargetStillValid)
            {
                _threat = senses.TargetPosition;
                _hasThreat = true;
            }
            else if (senses.WasHit)
            {
                _threat = senses.HitFrom;
                _hasThreat = true;
            }

            if (!_hasThreat || Horizontal(senses.Position, _threat) >= NpcBrainSettings.FleeDistance)
            {
                return Wander(senses);
            }

            if (senses.PathFailed)
            {
                // No way there: try the next spot.
                _fleeTry = (_fleeTry + 1) % FleeTries.Length;
            }

            (float turn, float reach) = FleeTries[_fleeTry];

            Vector3 away = senses.Position - _threat;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
            {
                away = Vector3.forward;
            }

            away = Quaternion.Euler(0f, turn, 0f) * away.normalized;
            _state = NpcBrainState.Flee;
            return new NpcIntent
            {
                State = _state,
                HasGoal = true,
                Goal = _threat + (away * (NpcBrainSettings.FleeDistance * reach)),
                Hurry = true,
                TargetId = -1,
            };
        }

        private void StartSearch(Vector3 where, float now)
        {
            _state = NpcBrainState.Search;
            _lastSeen = where;
            _searchUntil = now + NpcBrainSettings.SearchSeconds;
        }

        private NpcIntent Search(in NpcSenses senses)
        {
            if (senses.Breaking)
            {
                _searchUntil = Mathf.Max(_searchUntil, senses.Now + NpcBrainSettings.SearchSeconds);
            }

            if (senses.Now >= _searchUntil || senses.PathFailed)
            {
                DropTarget();
                return Wander(senses);
            }

            bool arrived = Horizontal(senses.Position, _lastSeen) <= NpcBrainSettings.ArriveDistance;
            return new NpcIntent
            {
                State = _state,
                HasGoal = !arrived,
                Goal = _lastSeen,
                Hurry = true,
                TargetId = _targetId,
            };
        }

        private NpcIntent Wander(in NpcSenses senses)
        {
            if (_state == NpcBrainState.Wander)
            {
                bool arrived = Horizontal(senses.Position, _wanderGoal) <= NpcBrainSettings.ArriveDistance;
                if (!arrived && !senses.PathFailed)
                {
                    return new NpcIntent { State = _state, HasGoal = true, Goal = _wanderGoal, TargetId = -1 };
                }

                _state = NpcBrainState.Idle;
                _idleUntil = senses.Now + Mathf.Lerp(NpcBrainSettings.MinIdleSeconds, NpcBrainSettings.MaxIdleSeconds,
                    (float)_random.NextDouble());
            }

            if (_state != NpcBrainState.Idle)
            {
                _state = NpcBrainState.Idle;
                _idleUntil = senses.Now + NpcBrainSettings.MinIdleSeconds;
            }

            if (senses.Now < _idleUntil)
            {
                return Hold();
            }

            _state = NpcBrainState.Wander;
            float angle = (float)(_random.NextDouble() * Mathf.PI * 2f);
            float distance = Mathf.Lerp(1f, _settings.WanderRadius, (float)_random.NextDouble());
            _wanderGoal = senses.Position + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
            return new NpcIntent { State = _state, HasGoal = true, Goal = _wanderGoal, TargetId = -1 };
        }

        private bool TryPickTarget(in NpcSenses senses, out NpcSeenTarget picked)
        {
            picked = default;
            if (senses.Seen == null)
            {
                return false;
            }

            float best = float.PositiveInfinity;
            for (int i = 0; i < senses.Seen.Count; i++)
            {
                NpcSeenTarget candidate = senses.Seen[i];
                float distance = Horizontal(senses.Position, candidate.Position);
                if (distance > _settings.VisionRange || distance >= best || _unreachableUntil.ContainsKey(candidate.Id))
                {
                    continue;
                }

                best = distance;
                picked = candidate;
            }

            return best < float.PositiveInfinity;
        }

        private static bool TryFindSeen(IReadOnlyList<NpcSeenTarget> seen, int id, out NpcSeenTarget target)
        {
            target = default;
            if (seen == null)
            {
                return false;
            }

            for (int i = 0; i < seen.Count; i++)
            {
                if (seen[i].Id == id)
                {
                    target = seen[i];
                    return true;
                }
            }

            return false;
        }

        private void DropTarget()
        {
            _targetId = -1;
            _state = NpcBrainState.Idle;
        }

        private NpcIntent Hold() => new() { State = _state, TargetId = _targetId };

        private void ForgetExpired(float now)
        {
            _expired.Clear();
            foreach (KeyValuePair<int, float> pair in _unreachableUntil)
            {
                if (now >= pair.Value)
                {
                    _expired.Add(pair.Key);
                }
            }

            foreach (int id in _expired)
            {
                _unreachableUntil.Remove(id);
            }
        }

        private static float Horizontal(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt((dx * dx) + (dz * dz));
        }
    }
}

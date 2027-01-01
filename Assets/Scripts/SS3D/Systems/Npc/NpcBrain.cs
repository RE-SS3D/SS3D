using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// A creature's decisions, as a small state machine. A hostile one (npcs.md §3–§4) wanders, notices the nearest person
    /// in sight, chases and keeps them, looks where they were last seen, gives up; badly hurt, it swims off until healed.
    /// A pet (§8) potters by single steps, keeps out of doorways, and runs off from whoever hurts it; a rat potters the same
    /// way and runs from anyone who comes close. Plain C#, ticked by
    /// <see cref="NpcSubSystem"/> a few times a second; it never touches the scene, so EditMode tests drive it with made-up
    /// senses.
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

        private static readonly Vector2Int[] Sides = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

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

        private float _lastNow = float.NaN;
        private int _attackerId = -1;
        private float _attackerSeenAt;
        private Vector2Int _stepGoal;
        private float _scurryUntil;

        private Vector3 _migrationGoal;
        private float _migrateUntil = float.NegativeInfinity;
        private int _migrationFailures;

        public NpcBrain(NpcBrainSettings settings, int seed)
        {
            _settings = settings;
            _random = new System.Random(seed);
        }

        public NpcBrainState State => _state;

        public int TargetId => _targetId;

        /// <summary>It is on its way somewhere, and stays awake with nobody near until it gets there.</summary>
        public bool IsMigrating => !float.IsNegativeInfinity(_migrateUntil);

        /// <summary>
        /// A hostile creature makes for <paramref name="goal"/> instead of wandering, until it is there, sees someone, finds no
        /// way several times (one in a school gets stuck behind another for a moment) or <paramref name="until"/> comes. Then it lives as any other.
        /// </summary>
        public void Migrate(Vector3 goal, float until)
        {
            _migrationGoal = goal;
            _migrateUntil = until;
            _migrationFailures = 0;
        }

        public NpcIntent Tick(in NpcSenses senses)
        {
            ForgetExpired(senses.Now);
            if (senses.IsDead || senses.Now >= _migrateUntil)
            {
                EndMigration();
            }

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

            if (_settings.Temperament == NpcTemperament.Pet)
            {
                return TickPet(senses);
            }

            if (_settings.Temperament == NpcTemperament.Timid)
            {
                return TickTimid(senses);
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
                EndMigration();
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

            if (_state == NpcBrainState.Search)
            {
                return Search(senses);
            }

            return IsMigrating ? KeepMigrating(senses) : Wander(senses);
        }

        private NpcIntent KeepMigrating(in NpcSenses senses)
        {
            if (senses.PathFailed)
            {
                _migrationFailures++;
            }

            if (_migrationFailures >= NpcBrainSettings.MigrationTries || Horizontal(senses.Position, _migrationGoal) <= NpcBrainSettings.MigrationArriveDistance)
            {
                EndMigration();
                return Wander(senses);
            }

            _state = NpcBrainState.Migrate;
            return new NpcIntent { State = _state, HasGoal = true, Goal = _migrationGoal, TargetId = -1 };
        }

        private void EndMigration() => _migrateUntil = float.NegativeInfinity;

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
                _idleUntil = senses.Now + Mathf.Lerp(_settings.MinIdleSeconds, _settings.MaxIdleSeconds,
                    (float)_random.NextDouble());
            }

            if (_state != NpcBrainState.Idle)
            {
                _state = NpcBrainState.Idle;
                _idleUntil = senses.Now + _settings.MinIdleSeconds;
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

        /// <summary>
        /// A pet (npcs.md §8): hurt, it runs off from whoever did it; otherwise it potters. It never hunts, searches or
        /// bites.
        /// </summary>
        private NpcIntent TickPet(in NpcSenses senses)
        {
            float deltaTime = SinceLastThink(senses.Now);
            _targetId = -1;
            if (senses.WasHit)
            {
                StartScurry(senses);
            }

            if (_state == NpcBrainState.Scurry)
            {
                if (KeepScurrying(senses))
                {
                    return Scurry(senses);
                }

                _state = NpcBrainState.Idle;
            }

            return Potter(senses, deltaTime);
        }

        /// <summary>
        /// A rat (npcs.md §8): runs by local steps from the nearest person within
        /// <see cref="NpcBrainSettings.TimidFleeDistance"/>, or from where a hit came from, until nobody has been that close
        /// for <see cref="NpcBrainSettings.TimidReleaseSeconds"/> (/tg/ mouse <c>run_away_from_target</c>); otherwise it
        /// potters. Cornered, it stays and faces them. It never hunts, searches or bites.
        /// </summary>
        private NpcIntent TickTimid(in NpcSenses senses)
        {
            float deltaTime = SinceLastThink(senses.Now);
            _targetId = -1;
            if (TryFindNearest(senses, NpcBrainSettings.TimidFleeDistance, out Vector3 nearest))
            {
                _threat = nearest;
                _scurryUntil = senses.Now + NpcBrainSettings.TimidReleaseSeconds;
            }
            else if (senses.WasHit)
            {
                _threat = senses.HitFrom;
                _scurryUntil = senses.Now + NpcBrainSettings.TimidReleaseSeconds;
            }

            if (senses.Now < _scurryUntil)
            {
                _state = NpcBrainState.Scurry;
                return Scurry(senses);
            }

            if (_state == NpcBrainState.Scurry)
            {
                _state = NpcBrainState.Idle;
            }

            return Potter(senses, deltaTime);
        }

        private static bool TryFindNearest(in NpcSenses senses, float range, out Vector3 nearest)
        {
            nearest = default;
            float best = range;
            bool found = false;
            if (senses.Seen == null)
            {
                return false;
            }

            for (int i = 0; i < senses.Seen.Count; i++)
            {
                float distance = Horizontal(senses.Position, senses.Seen[i].Position);
                if (distance <= best)
                {
                    best = distance;
                    nearest = senses.Seen[i].Position;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>Seconds since the last think (0 on the first), for the per-second idle chances.</summary>
        private float SinceLastThink(float now)
        {
            float deltaTime = float.IsNaN(_lastNow) ? 0f : Mathf.Max(0f, now - _lastNow);
            _lastNow = now;
            return deltaTime;
        }

        /// <summary>Who hurt it: the person in sight nearest where the hit came from; nobody if none is that close.</summary>
        private void StartScurry(in NpcSenses senses)
        {
            _state = NpcBrainState.Scurry;
            _threat = senses.HitFrom;
            _attackerId = -1;
            _attackerSeenAt = senses.Now;
            float best = NpcBrainSettings.AttackerMatchDistance;
            if (senses.Seen == null)
            {
                return;
            }

            for (int i = 0; i < senses.Seen.Count; i++)
            {
                float distance = Horizontal(senses.Seen[i].Position, senses.HitFrom);
                if (distance <= best)
                {
                    best = distance;
                    _attackerId = senses.Seen[i].Id;
                    _threat = senses.Seen[i].Position;
                }
            }
        }

        /// <summary>Runs until it's <see cref="NpcBrainSettings.FleeDistance"/> off, or hasn't seen the attacker for a while.</summary>
        private bool KeepScurrying(in NpcSenses senses)
        {
            if (_attackerId >= 0 && TryFindSeen(senses.Seen, _attackerId, out NpcSeenTarget attacker))
            {
                _threat = attacker.Position;
                _attackerSeenAt = senses.Now;
            }

            return Horizontal(senses.Position, _threat) < NpcBrainSettings.FleeDistance
                && senses.Now - _attackerSeenAt < NpcBrainSettings.ScurryUnseenSeconds;
        }

        private NpcIntent Scurry(in NpcSenses senses)
        {
            NpcIntent intent = new() { State = _state, TargetId = -1, Danger = _threat };
            Vector2Int here = NpcLocalStep.Cell(senses.Position);
            if (senses.Area == null || !NpcLocalStep.TryStepAway(senses.Area, here, _threat, avoidDoors: false, out Vector2Int next))
            {
                return intent; // Cornered: it stays, facing the danger.
            }

            intent.HasGoal = true;
            intent.Goal = NpcLocalStep.World(next);
            intent.Hurry = true;
            intent.Local = true;
            intent.AwayFromDanger = true;
            return intent;
        }

        /// <summary>
        /// Mostly stands; now and then a step to a free tile, a spin or a bark (/tg/ <c>idle_dog</c>). Never steps onto a
        /// door's tile or one beside it, and steps off one it finds itself on, so it doesn't hold an airlock open by idling.
        /// </summary>
        private NpcIntent Potter(in NpcSenses senses, float deltaTime)
        {
            Vector2Int here = NpcLocalStep.Cell(senses.Position);
            if (_state == NpcBrainState.Wander)
            {
                if (here != _stepGoal && !senses.PathFailed)
                {
                    return StepTo(_stepGoal);
                }

                _state = NpcBrainState.Idle;
            }

            _state = NpcBrainState.Idle;
            INpcArea area = senses.Area;
            if (area != null && NpcLocalStep.IsByDoor(area, here) && TryStepOffDoor(area, here, out Vector2Int off))
            {
                return StepTo(off);
            }

            NpcIntent intent = Hold();
            if (Chance(_settings.BarkChancePerSecond, deltaTime))
            {
                intent.Bark = true;
            }

            if (Chance(_settings.SpinChancePerSecond, deltaTime))
            {
                intent.Spin = true;
                return intent;
            }

            if (area != null && Chance(_settings.StepChancePerSecond, deltaTime)
                && NpcLocalStep.TryStepRandom(area, here, _random.NextDouble(), avoidDoors: true, out Vector2Int next))
            {
                NpcIntent step = StepTo(next);
                step.Bark = intent.Bark;
                return step;
            }

            return intent;
        }

        /// <summary>Away from the nearest door beside it (or under it); a doorway takes two steps to leave.</summary>
        private static bool TryStepOffDoor(INpcArea area, Vector2Int here, out Vector2Int next)
        {
            Vector2Int door = here;
            if (!area.IsDoor(here))
            {
                foreach (Vector2Int side in Sides)
                {
                    if (area.IsDoor(here + side))
                    {
                        door = here + side;
                        break;
                    }
                }
            }

            if (NpcLocalStep.TryStepRandom(area, here, 0.0, avoidDoors: true, out next))
            {
                return true;
            }

            return NpcLocalStep.TryStepAway(area, here, NpcLocalStep.World(door), avoidDoors: false, out next)
                && !area.IsDoor(next);
        }

        private NpcIntent StepTo(Vector2Int cell)
        {
            _state = NpcBrainState.Wander;
            _stepGoal = cell;
            return new NpcIntent
            {
                State = _state,
                HasGoal = true,
                Goal = NpcLocalStep.World(cell),
                Local = true,
                TargetId = -1,
            };
        }

        /// <summary>A chance a second, over <paramref name="deltaTime"/> seconds.</summary>
        private bool Chance(float perSecond, float deltaTime) =>
            perSecond > 0f && deltaTime > 0f && _random.NextDouble() < 1f - Mathf.Pow(1f - Mathf.Min(perSecond, 1f), deltaTime);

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

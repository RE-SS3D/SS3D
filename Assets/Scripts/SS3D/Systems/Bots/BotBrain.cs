using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// The Cleanbot's rules (bots.md §3, /tg/ <c>cleanbot_ai.dm</c>): every few seconds it looks for mess, goes to the nearest
    /// it can reach, cleans it, and with patrol on wanders when there is none. Plain C#; the station is asked through
    /// <see cref="IBotStation"/>.
    /// </summary>
    public sealed class BotBrain
    {
        public const float LookSeconds = 3f;
        public const float CleanSeconds = 2f;

        /// <summary>How long mess it can't get to is left alone.</summary>
        public const float IgnoreSeconds = 180f;

        /// <summary>A trip that takes longer than this is given up.</summary>
        public const float GiveUpSeconds = 30f;

        public const float PatrolPauseSeconds = 1f;

        private readonly BotClaims _claims;
        private readonly int _bot;
        private readonly Dictionary<Vector2Int, float> _ignoredUntil = new();
        private readonly List<Vector2Int> _found = new();
        private readonly List<Vector2Int> _forgotten = new();

        private Vector2Int? _mess;
        private Vector2Int? _patrol;
        private Vector2Int _stand;
        private bool _cleaning;
        private float _cleanDoneAt;
        private float _giveUpAt;
        private float _nextLookAt;
        private float _nextPatrolAt;

        public BotBrain(BotClaims claims, int bot)
        {
            _claims = claims;
            _bot = bot;
        }

        /// <summary>The mess it is going to or cleaning; null for none.</summary>
        public Vector2Int? Target => _mess;

        /// <summary>Drops what it was doing: switched off or destroyed.</summary>
        public void Stop()
        {
            Drop();
            _patrol = null;
            _nextLookAt = 0f;
        }

        /// <param name="tile">The tile the bot is on.</param>
        /// <param name="pathFailed">The last order to move found no way.</param>
        public BotOrder Think(float now, Vector2Int tile, bool patrols, bool pathFailed, IBotStation station)
        {
            if (_cleaning)
            {
                return KeepCleaning(now, tile, station);
            }

            if (_mess is Vector2Int mess)
            {
                if (!station.HasMess(mess))
                {
                    Drop();
                }
                else if (station.InReach(tile, mess))
                {
                    return StartCleaning(now);
                }
                else if (pathFailed || now >= _giveUpAt)
                {
                    Ignore(now, mess);
                    Drop();
                }
                else
                {
                    return BotOrder.MoveTo(_stand);
                }
            }

            if (now >= _nextLookAt && Look(now, tile, station, out BotOrder found))
            {
                return found;
            }

            if (!patrols)
            {
                _patrol = null;
                return BotOrder.Wait;
            }

            return Patrol(now, tile, pathFailed, station);
        }

        private bool Look(float now, Vector2Int tile, IBotStation station, out BotOrder order)
        {
            order = BotOrder.Wait;
            _nextLookAt = now + LookSeconds;
            Forget(now);
            station.FindMess(tile, _found);
            foreach (Vector2Int mess in _found)
            {
                if (_ignoredUntil.ContainsKey(mess) || _claims.IsTaken(mess, _bot))
                {
                    continue;
                }

                if (station.InReach(tile, mess))
                {
                    Take(mess, tile);
                    order = StartCleaning(now);
                    return true;
                }

                BotRoute route = station.RouteTo(tile, mess, out Vector2Int stand);
                if (route == BotRoute.NotYet)
                {
                    _nextLookAt = now;
                    return false;
                }

                if (route == BotRoute.None)
                {
                    Ignore(now, mess);
                    continue;
                }

                Take(mess, stand);
                _giveUpAt = now + GiveUpSeconds;
                order = BotOrder.MoveTo(stand);
                return true;
            }

            return false;
        }

        private BotOrder Patrol(float now, Vector2Int tile, bool pathFailed, IBotStation station)
        {
            if (_patrol is Vector2Int goal)
            {
                if (tile != goal && !pathFailed && now < _giveUpAt)
                {
                    return BotOrder.MoveTo(goal);
                }

                _patrol = null;
                _nextPatrolAt = now + PatrolPauseSeconds;
                return BotOrder.Wait;
            }

            if (now < _nextPatrolAt)
            {
                return BotOrder.Wait;
            }

            BotRoute route = station.PatrolPoint(tile, out Vector2Int next);
            if (route != BotRoute.Open)
            {
                _nextPatrolAt = route == BotRoute.None ? now + PatrolPauseSeconds : now;
                return BotOrder.Wait;
            }

            _patrol = next;
            _giveUpAt = now + GiveUpSeconds;
            return BotOrder.MoveTo(next);
        }

        private BotOrder StartCleaning(float now)
        {
            _cleaning = true;
            _cleanDoneAt = now + CleanSeconds;
            return BotOrder.Clean;
        }

        private BotOrder KeepCleaning(float now, Vector2Int tile, IBotStation station)
        {
            // Someone else mopped it, or the bot was pushed off: forget it and look again.
            if (_mess is Vector2Int mess && station.HasMess(mess) && station.InReach(tile, mess))
            {
                if (now < _cleanDoneAt)
                {
                    return BotOrder.Clean;
                }

                station.Clean(mess);
            }

            Drop();
            return BotOrder.Wait;
        }

        private void Take(Vector2Int mess, Vector2Int stand)
        {
            _claims.Take(mess, _bot);
            _mess = mess;
            _stand = stand;
            _patrol = null;
        }

        private void Drop()
        {
            if (_mess is Vector2Int mess)
            {
                _claims.Release(mess, _bot);
            }

            _mess = null;
            _cleaning = false;
        }

        private void Ignore(float now, Vector2Int mess) => _ignoredUntil[mess] = now + IgnoreSeconds;

        private void Forget(float now)
        {
            _forgotten.Clear();
            foreach (KeyValuePair<Vector2Int, float> ignored in _ignoredUntil)
            {
                if (now >= ignored.Value)
                {
                    _forgotten.Add(ignored.Key);
                }
            }

            foreach (Vector2Int tile in _forgotten)
            {
                _ignoredUntil.Remove(tile);
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// Which beacon one bot is heading for (/tg/ <c>bot_patrol.bt.json</c>): the nearest to start with, then each one's next.
    /// The target is kept while it cleans on the way. Plain C#.
    /// </summary>
    public sealed class BotPatrolRoute
    {
        private string _target;
        private string _last;

        /// <summary>The beacon to head for from <paramref name="from"/>; false when there is none to go to.</summary>
        public bool TryGetTarget(IReadOnlyList<PatrolBeacon> beacons, Vector2Int from, out PatrolBeacon target)
        {
            if (_target != null && TryFind(beacons, _target, out target))
            {
                if (target.Cell != from)
                {
                    return true;
                }

                Skip();
            }

            _target = null;
            if (_last != null && TryFind(beacons, _last, out PatrolBeacon last)
                && TryFind(beacons, last.Next, out target) && target.Cell != from)
            {
                _target = target.Name;
                return true;
            }

            // No chain to follow: the nearest one it isn't on, and not the one it just left unless that's all there is.
            bool found = false;
            int nearest = int.MaxValue;
            target = default;
            foreach (PatrolBeacon beacon in beacons)
            {
                int distance = (beacon.Cell - from).sqrMagnitude;
                if (distance == 0)
                {
                    continue;
                }

                if (beacon.Name == _last)
                {
                    distance = int.MaxValue - 1;
                }

                if (distance < nearest)
                {
                    nearest = distance;
                    target = beacon;
                    found = true;
                }
            }

            _target = found ? target.Name : null;
            return found;
        }

        /// <summary>Done with the target, reached or not: on to the one after it.</summary>
        public void Skip()
        {
            if (_target != null)
            {
                _last = _target;
                _target = null;
            }
        }

        private static bool TryFind(IReadOnlyList<PatrolBeacon> beacons, string name, out PatrolBeacon found)
        {
            foreach (PatrolBeacon beacon in beacons)
            {
                if (!string.IsNullOrEmpty(name) && beacon.Name == name)
                {
                    found = beacon;
                    return true;
                }
            }

            found = default;
            return false;
        }
    }
}

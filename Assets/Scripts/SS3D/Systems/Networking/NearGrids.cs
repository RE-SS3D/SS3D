using System.Collections.Generic;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Networking
{
    /// <summary>
    /// Server: the moving grids a player's client has the parts of. One answer per grid, from how far the body is from its
    /// hull or from where that is about to appear, so a client gets all of a grid or none of it. The grid's root isn't asked about: every client has it, for the
    /// items and bodies aboard are placed relative to it.
    /// </summary>
    public sealed class NearGrids
    {
        /// <summary>
        /// A client gets a grid's parts when its hull is this near (metres). It sees 48 m of station, and a grid coming on at
        /// 10 m/s covers 20 m in the 2 s that its parts may take (<see cref="ObserverPacer.MostTicks"/>). A body that just appeared waits
        /// longer for the station, but not for these: they go first (<see cref="ObserverPacer.HullSqrDistance"/>).
        /// </summary>
        public const float ShowMetres = 72f;

        /// <summary>It keeps them until the hull is further than this.</summary>
        public const float KeepMetres = 96f;

        private readonly HashSet<ShuttleGrid> _near = new();

        public static bool IsNear(float metres, bool already) => metres <= (already ? KeepMetres : ShowMetres);

        public bool Contains(ShuttleGrid grid) => _near.Contains(grid);

        /// <summary>Judges every grid from <paramref name="position"/>; whether one has come near since the last time.</summary>
        public bool Update(IReadOnlyList<ShuttleGrid> grids, Vector3 position)
        {
            if (_near.Count > 0)
            {
                _near.RemoveWhere(grid => grid == null);
            }

            bool came = false;
            for (int i = 0; i < grids.Count; i++)
            {
                bool already = _near.Contains(grids[i]);
                if (!IsNear(grids[i].ServerDistanceFromWay(position), already))
                {
                    _near.Remove(grids[i]);
                }
                else if (!already)
                {
                    came = true;
                    _near.Add(grids[i]);
                }
            }

            return came;
        }
    }
}
